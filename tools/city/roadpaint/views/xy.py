# xy.py ROAD:station:y .. -> world | ROAD@FILE (columns 6, 7 = x, z) -> station, y beside my edge
import sys; sys.path[:0]=['.']; A=sys.argv[1:]; sys.argv=['x']
import numpy as np,lapview as V
O=V.lap7.final()[0]
for q in A:
    if '@' in q:
        nm,f=q.split('@'); r=O[nm]
        for l in open(f):
            v=l.split('\t')
            try: P=np.array([[float(v[5]),float(v[6])]])
            except Exception: continue
            if not np.isfinite(P).all(): continue
            s,y=(float(t) for t in V.proj(r,P)[0])
            if s==s: j=int(s); print(nm,'%.1f %.2f  ER %.2f lo %.2f'%(s,y,r.ER[j],r.lo[j]))
    else:
        nm,a,y=q.split(':'); r=O[nm]; a,y=float(a),float(y); j=int(a); print(nm,a,y,'%.2f %.2f'%tuple(r.B.M[j]+(a-j)*r.B.T[j]+r.B.N[j]*y))
