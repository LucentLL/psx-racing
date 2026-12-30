# WALKS THROUGH ISLANDS (12-26): where a median or a corner island has a path for the crosswalk, cut through it at street level.
#
#   py -3 tools\city\isle_walks.py <folder of the county's pavement layers> <out charlotte_islewalks.bytes>
#
# The county draws the walk through an island as a sidewalk of its own: a small piece that touches no other sidewalk. This writes a point per metre of
# each such piece (the builder asks only "is there a path near this crosswalk's line, on this island?" and lays its own along the crosswalk).
# It is county data made smaller: it stays out of the repo and out of the player (bake only, .gitignore).
#
# File: 'IWLK', int32 version 1, int32 count, count x (float32 x, float32 z) in city metres.
import struct, sys, numpy as np
import county_pavement as cp
from shapely.geometry import Point
from shapely.strtree import STRtree

MIN_M2, MAX_M2, APART_M, STEP_M = 3.0, 120.0, 0.6, 1.0

def main(folder, out):
    co = cp.County(folder.rstrip('/\\') + '\\Impervious_RightOfWay.gpkg'); W = [g[-1] for g in co.query(-60000, -60000, 60000, 60000, subtheme='Sidewalk')]
    W = [g for g in W if g is not None and not g.is_empty]; tree = STRtree(W); pts = []; kept = 0
    for i, g in enumerate(W):
        if not MIN_M2 <= g.area <= MAX_M2: continue
        b = g.buffer(APART_M)
        if any(int(j) != i and b.intersects(W[int(j)]) for j in tree.query(b)): continue
        kept += 1; x0, z0, x1, z1 = g.bounds; c = g.representative_point(); P = [(c.x, c.y)]
        P += [(x, z) for x in np.arange(x0, x1, STEP_M) for z in np.arange(z0, z1, STEP_M) if g.contains(Point(x, z))]; pts += P
    with open(out, 'wb') as f:
        f.write(b'IWLK' + struct.pack('<ii', 1, len(pts))); f.write(np.array(pts, '<f4').tobytes())
    print('%d sidewalk pieces, %d stand alone (%.0f to %.0f m2), %d points' % (len(W), kept, MIN_M2, MAX_M2, len(pts)))

if __name__ == '__main__': main(*sys.argv[1:3])
