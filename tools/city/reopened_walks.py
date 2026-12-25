# REOPENED STREETS (12-25): the surveyed road sides (county_walks.bytes) for a road file with streets behind the ones it had.
#
#   py -3 tools\city\reopened_walks.py <new charlotte_city.bytes> <old county_walks.bytes> <out county_walks.bytes> <the county's survey .gpkg>
#
# The old streets' records stay byte for byte (the whole city takes hours); only the new streets are measured, by county_pavement.py's own rule.
# The survey and both walks files are the county's data: they stay outside the repo. plan_extend.py reads the result.
import os, struct, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import county_pavement as cp


def main():
    new, src, dst, survey = sys.argv[1:5]
    _, _, edges, _ = cp.read_map(new); b = open(src, 'rb').read(); m, v, n0 = struct.unpack_from('<4sii', b, 0)
    if m != b'PCWK' or v != 1 or n0 > len(edges): raise SystemExit('not the walks of an older road file')
    gp, res = cp.County(survey), {}
    for ei in range(n0, len(edges)):
        r = cp.edge_sides(gp, edges[ei])
        if r: res[ei - n0] = r
        print(ei, edges[ei]['name'], 'measured' if r else 'nothing measured', [None if q is None else len(q) for q in r[1]] if r else '')
    cp.write_walks(dst + '.part', dst + '.tsv', edges[n0:], res); t = open(dst + '.part', 'rb').read(); os.remove(dst + '.part')
    open(dst, 'wb').write(struct.pack('<4sii', b'PCWK', 1, len(edges)) + b[12:] + t[12:]); print('walks for %d streets, %d of them new' % (len(edges), len(edges) - n0))


if __name__ == '__main__': main()
