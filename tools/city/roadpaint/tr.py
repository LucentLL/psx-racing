# tr.py : small helpers for writing a trace (raw file) by script
import numpy as np
P='C:/Users/mcgee/PSXWork/lanes145/paint/b1/raw/'
class T:
    def __init__(s,n): s.n=n; s.L=['# %s, read by LANES 12-29 off rd3.py, crops.py, soft.py and b1mid.py sheets. photo shift: applied'%n]
    def __call__(s,*l): s.L+=l
    def f(s,name): s.L.append('frame '+name)
    def dash(s,k,D,v,tail=''):   # D = [(from,to)..] in u ; v number or [(u,v)..]
        g=(lambda u:float(np.interp(u,[p[0] for p in v],[p[1] for p in v]))) if isinstance(v,(list,tuple)) else (lambda u:v)
        D=sorted(D); u0,u1=D[0][0],D[-1][1]; mid=[p[0] for p in v if u0+1<p[0]<u1-1] if isinstance(v,(list,tuple)) else []
        Q=[(u0,g(u0))]+[(m,g(m)) for m in sorted(mid)]+[(u1,g(u1))]; c=lambda u:sum(np.hypot(b[0]-a[0],b[1]-a[1])*min(1,max(0,(u-a[0])/(b[0]-a[0]))) for a,b in zip(Q,Q[1:]))
        s.L.append('%s %s n=%d dashes=%s%s'%(k,' '.join('%.2f,%.2f'%q for q in Q),len(D),','.join('%.2f:%.2f'%(c(a),c(b)) for a,b in D),tail))
    def dots(s,C,v,h=.45,k='WD',tail=''): s.dash(k,[(c-h,c+h) for c in C],v,tail)
    def cw(s,A,B,C,D,rungs=None,rungs2=None,by='v',style='ladder2',tail=''):   # first long side A->B, second D->C ; rungs = values of v (or u) on the first side, rungs2 on the second
        def at(p,q,x): i=0 if by=='u' else 1; t=(x-p[i])/(q[i]-p[i]); return t*np.hypot(q[0]-p[0],q[1]-p[1])
        r=''
        if rungs is not None: r=' rungs='+','.join('%.2f'%at(A,B,x) for x in rungs)+' rungs2='+','.join('%.2f'%at(D,C,x) for x in (rungs2 or rungs))
        s.L.append('CW %s style=%s%s%s'%(' '.join('%.2f,%.2f'%tuple(p) for p in (A,B,C,D)),style,r,tail))
    def tee(s,U,v,up=.45,w=.5):
        for u in U: s.L+=['W1 %.2f,%.2f %.2f,%.2f fix'%(u-w,v,u+w,v),'W1 %.2f,%.2f %.2f,%.2f fix'%(u,v,u,v+up)]
    def ar(s,u,v,d,k): s.L.append('AR %.2f,%.2f dir=%d kind=%s'%(u,v,d,k))
    def save(s): open(P+s.n+'.txt','w').write('\n'.join(s.L)+'\n')
