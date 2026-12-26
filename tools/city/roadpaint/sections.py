# PAINT_ZONES=folder sections.py FRAME u0 u1 du : painted lines along the frame at stations: kind v
import sys; A=sys.argv[1:]; sys.argv=['x']
import numpy as np, paintplan as pp, paintzones as Z
fr=A[0]; pl=Z.ZONES[fr]['file']; O,d,n=Z.frame(fr)
L=[]
for it in pp.load(Z.DIR+'/%s.txt'%pl):
    if it['kind'] in pp.LINES:
        X=np.asarray(it['xy'])-O; L.append((it['kind'],np.c_[X@d,X@n]))
for u in np.arange(float(A[1]),float(A[2])+.1,float(A[3])):
    r=[]
    for k,P in L:
        for a,b in zip(P,P[1:]):
            if (a[0]<=u)!=(b[0]<=u) and abs(b[0]-a[0])>.5*np.hypot(*(b-a)): r.append((a[1]+(b[1]-a[1])*(u-a[0])/(b[0]-a[0]),k))
    r.sort(reverse=True); print('%6.0f '%u,'  '.join('%s %.2f'%(k,v) for v,k in r if abs(v)<32))
