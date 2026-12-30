# finds.py FINDS : the gate's finds of the lap at the stations of the profile, with the line they lie on (metres beside the profile's nearest line)
import sys,csv; sys.path[:0]=['.']; F=sys.argv[1]
import lap7,numpy as np
O,c=lap7.roads(False); R=[]
for q in csv.DictReader(open(F,encoding='utf-8'),delimiter='\t'):
    p=np.array([float(q['x']),float(q['z'])]); best=None
    for nm,r in O.items():
        d=np.hypot(*(r.B.M-p).T); j=int(d.argmin())
        if d[j]<25:
            y=float((p-r.B.M[j])@r.B.N[j]); L=[(abs(v[j]-y),k,float(v[j]-y)) for k,v in (('yellow/left edge',r.EL-.4),('right edge',r.ER+.45)) if np.isfinite(v[j])]+[(abs(b-y),'line under lane %d'%z.k,float(b-y)) for z,x_,y_ in r.band for b in(y_[j],) if np.isfinite(b)]
            L.sort(); s=(0 if r.ER[j]-3<y<r.EL[j]+3 else 1,d[j],nm,j,round(y,1),(L[0][1],round(L[0][2],2)) if L else None, 'J' if r.iJ[j] else '',min((abs(a-j) for a in r.s0)))
            if best is None or s<best: best=s
    R.append((best[2:] if best else ('-',0),q['class'],q['size'],q['piece'],q.get('note')))
R.sort(key=lambda t:(t[0][0],t[0][1]))
for b,*w in R: print(*b,'|',*w)
