# waypoints of a built stage out of its scene file
import sys,re,numpy as np
f,o=sys.argv[1:3]; on=False; P=[]
for l in open(f,encoding='utf-8',errors='replace'):
    if l.startswith('  waypoints:'): on=True; P=[]; continue
    if on:
        m=re.match(r'\s*- \{x: ([-\d.e]+), y: ([-\d.e]+), z: ([-\d.e]+)\}',l)
        if m: P.append([float(q) for q in m.groups()])
        else:
            on=False
            if len(P)>100: break
P=np.array(P); print(P.shape,P[:2]); np.save(o,P)
