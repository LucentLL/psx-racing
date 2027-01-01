"""THE OPEN FLOOR OF A SHELL WITH REAL PARTS UNDER IT (UNDER THE CAR: REAL PARTS, InspectionGear.cs; typex154-1231).

On the hoist, on its roof or with a wheel off such a car is drawn with a copy of its own shell that has no painted floor, no wheel tub liner
and no modeled pipe: the kit's own stand there. Which faces those are is told here, by the delivery's objects and by the patch of
the sheet they wear, for each of the shell's four bodies (shut / open, lamps down / up). Editor/RunningGearCut.cs makes the meshes.

  py -I tools/carmodels/floorcut.py <shell>        after export_models.mjs; writes converted/<dir>/floor<pose>.txt: centre and normal
                                                   of every face to leave out, in the game's frame (Unity's: x negated)
"""
import json, os, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); MODELS = os.path.join(HERE, '..', '..', 'Assets', 'PSXRacing', 'Art', 'Car', 'Models')
# shell: its converted folder; per object the boxes of the 2048 x 1024 sheet (x0 y0 x1 y1) that are floor, liner or pipe
FLOOR = (1024, 0, 1656, 1024); LINER = (930, 915, 992, 1024); STEEL = (496, 915, 558, 1024)
CARS = {'fastback_96': ('fastback_96_1231', {'Body': (FLOOR, LINER, STEEL), 'TubReturns': (LINER,)})}


def read(path):
    v, t, f = [], [], []
    for l in open(path, encoding='utf-8-sig'):
        if l.startswith('v '): v.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '): t.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('f '):
            q = [[int(y) - 1 for y in x.split('/')[:2]] for x in l.split()[1:]]
            if len(q) != 3: raise SystemExit('%s: a face with %d corners' % (path, len(q)))
            f.append(q)
    f = np.array(f); return np.array(v)[f[..., 0]], np.array(t)[f[..., 1]]


def main(key):
    folder, rule = CARS[key]; parts = json.load(open(os.path.join(MODELS, key, key + '_parts.json')))
    loose = {p['name'] for p in parts['panels'] + parts['loose']}; out = os.path.join(HERE, 'converted', folder)
    for pose, want in (('', lambda o: o['set'] == 'closed'), ('_lampsup', lambda o: o['set'] == 'closed'),
                       ('_open', lambda o: not o['carrier']), ('_open_up', lambda o: not o['carrier'])):
        P, U = read(os.path.join(MODELS, key, key + pose + '.obj')); c = U.mean(1) % 1 * [2048, 1024]; c[:, 1] = 1024 - c[:, 1]
        # the exporter writes the objects one after the other; only the lamps' own objects change their size with the pose
        names = [o['name'] for o in parts['objects'] if want(o)]; count = {o['name']: o['tris'] for o in parts['objects']}
        src = os.path.join(out, folder + ('_up' if pose.endswith('up') else '') + '.obj'); seen, n = {}, None
        for l in open(src, encoding='utf-8'):
            if l.startswith('o '): n = l[2:].strip()
            elif l.startswith('f '): seen[n] = seen.get(n, 0) + 1
        if sum(seen[n] for n in names) != len(P): raise SystemExit('%s%s: %d faces, its objects have %d' % (key, pose, len(P), sum(seen[n] for n in names)))
        owner = np.concatenate([[n] * seen[n] for n in names]); cut = np.zeros(len(P), bool); told = []
        for o, boxes in rule.items():
            for x0, y0, x1, y1 in boxes:
                m = (owner == o) & (c[:, 0] > x0) & (c[:, 0] < x1) & (c[:, 1] > y0) & (c[:, 1] < y1); cut |= m; told.append('%s %d' % (o, m.sum()))
        q = P[cut] * [-1, 1, 1]; nrm = np.cross(q[:, 2] - q[:, 0], q[:, 1] - q[:, 0]); nrm /= np.maximum(np.linalg.norm(nrm, axis=1)[:, None], 1e-12)
        with open(os.path.join(out, 'floor' + pose + '.txt'), 'w', newline='\n') as f:
            for a, b in zip(q.mean(1), nrm): f.write('%.6f %.6f %.6f %.3f %.3f %.3f\n' % (*a, *b))
        lo, hi = q.reshape(-1, 3).min(0), q.reshape(-1, 3).max(0)
        print('%s%-9s %5d of %5d faces out (%s), y %.2f..%.2f, z %.2f..%.2f' % (key, pose, cut.sum(), len(P), ', '.join(told), lo[1], hi[1], lo[2], hi[2]))


if __name__ == '__main__': main(sys.argv[1])
