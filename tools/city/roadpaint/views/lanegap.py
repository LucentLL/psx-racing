# where the outermost turn lane (either side) stands off the curb: left bays more than .55 m, right-turn lanes more than .75 m; and arrows of such lanes
import sys; sys.path[:0]=['.']; sys.argv=['x']
import numpy as np,lapview as V
O=V.lap7.final()[0]
from profile import runs
for nm,r in O.items():
    g=r.g; J=np.zeros(len(g),bool)
    for a,b in r.J: J[int(a):int(b)+1]=True
    for sd in 'LR':
        TL=np.zeros(len(g),bool)
        for z in r.slots:
            if z.kind==sd: TL|=(g>=z.o1-2)&(g<=z.c0)
        d=(r.EL-r.hi) if sd=='L' else (r.lo-r.ER); lim=.55 if sd=='L' else .75
        bad=TL&~J&np.isfinite(d)&(np.nan_to_num(d)>lim)
        for a,b,x in runs(list(bad)):
            if x and b-a>=4:
                ar=[(round(q[0],1),q[1]) for q in (getattr(r,'photo_arrows',None) or ()) if a-1<=q[0]<=b+1 and (q[1] in(1,3,5) if sd=='L' else q[1] in(4,5,6))]
                m=int((a+b)//2); x_=r.xy(np.zeros(len(g)))[m]
                print('%-26s %s %5d-%-5d gap %.2f mean %.2f max  (%.0f,%.0f) arrows %s'%(nm,sd,a,b,np.nanmean(d[a:b]),np.nanmax(d[a:b]),x_[0],x_[1],ar),flush=True)
