# ROADSALL (12-21): THE MAP'S TURN BAYS AGAINST THE LANE PLAN'S ONE COUNT A ROAD.
#
# lane_plan.py gives a road between two junctions ONE lane count, the one its long steady stretch holds. The last 20 to 100 m
# before a junction are often wider for real: a left- or right-turn bay. DOT-3 (PSX_CITY_TURNLANES) paints exactly those from
# OpenStreetMap's turn:lanes, where the tag's count is the game's. With both on, 212 pieces (215 approach directions) that
# carry such a tag lost the lanes it speaks of - and the county's own survey holds them: on 194 of the 199 surveyed pieces
# the pavement is 3.0 m or more PER TAGGED LANE (a three-lane approach is typically 14 to 17 m wide). A driver met a two-lane
# road 15 m wide with no turn lane and no arrow at a real turn bay.
#
# THE RULE: a piece whose turn:lanes tag fits the lanes the game draws there keeps them, unless its own surveyed width is
# under BAY_LANE_M a lane. Not surveyed: the map's word stands (nothing speaks against it). The road's other pieces keep the
# plan's count; the bay opens where the map puts it, with its own taper.
import os, struct

TURN = 1 | 2 | 4 | 16 | 32 | 64          # the tag's lane byte: any left or right
BAY_LANE_M = 2.7


def read_lset(city, form='<BB'):
    b = open(city, 'rb').read(); _, _, nsec = struct.unpack_from('<Iii', b, 0)
    for i in range(nsec):
        tag, off, ln = struct.unpack_from('<4sii', b, 12 + 12 * i)
        if tag == b'LSET':
            n, = struct.unpack_from('<i', b, off)
            return [struct.unpack_from(form, b, off + 4 + 8 * k) for k in range(n)]
    return None


def read_turnlanes(path):
    if not os.path.exists(path): return {}
    b = open(path, 'rb').read(); n, = struct.unpack_from('<i', b, 8); p = 12; out = {}
    for _ in range(n):
        way, nf, nb = struct.unpack_from('<IBB', b, p); p += 6
        out[way] = (b[p:p + nf], b[p + nf:p + nf + nb]); p += nf + nb
    return out


def split_of(prof, profiles):
    """The profile's own lanes each way (RoadProfiles.DefaultSplit): what a changed edge gets."""
    _, oneway, lanes, _, _ = profiles[prof]
    if oneway: return lanes, 0
    return (lanes // 2, lanes // 2) if lanes % 2 == 0 else ((lanes - 1) // 2, (lanes - 1) // 2)


def keep_mapped_bays(city, edges, walks, new_prof, profiles, spike):
    """new_prof changed in place; returns (kept edges, kept on the map's word alone, given up: too narrow)."""
    lset = read_lset(city); tags = read_turnlanes(os.path.join(os.path.dirname(os.path.abspath(city)), 'charlotte_turnlanes.bytes'))
    kept, unsurveyed, narrow = [], 0, 0
    if not lset or not tags: return kept, unsurveyed, narrow
    for e in edges:
        i = e['i']; old, new = e['prof'], new_prof[i]
        if new == old or profiles[new][2] == profiles[old][2]: continue
        tag = tags.get(e['way'])
        if tag is None or i >= len(lset): continue
        was, will = lset[i], split_of(new, profiles); lost = False
        for d in (0, 1):
            if d == 1 and e['oneway']: continue
            if any(x & TURN for x in tag[d]) and len(tag[d]) == was[d] and len(tag[d]) != will[d]: lost = True
        if not lost: continue
        Ls = [x[1] if x[0] else None for x in walks[i][2]]; Rs = [x[2] if x[0] else None for x in walks[i][2]]
        w = sorted(Ls[k] + Rs[k] for k in range(len(Ls)) if Ls[k] is not None and Rs[k] is not None and not spike(Ls, k) and not spike(Rs, k))
        if w and w[len(w) // 2] < BAY_LANE_M * profiles[old][2]: narrow += 1; continue
        if not w: unsurveyed += 1
        new_prof[i] = old; kept.append(i)
    return kept, unsurveyed, narrow
